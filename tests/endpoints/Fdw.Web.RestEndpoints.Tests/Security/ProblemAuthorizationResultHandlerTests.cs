using System.IO;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>
/// Unit tests for <see cref="ProblemAuthorizationResultHandler"/> (FDW-2271): a refusal by the authorization middleware answers with the problem body and the request's reference.
/// </summary>
public sealed class ProblemAuthorizationResultHandlerTests
{
    private static DefaultHttpContext BuildContext(string? policyName)
    {
        // Why request services: writing a JSON result asks the request's services for its serializer options, and every real request has them.
        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, "42")], "Bearer"));
        var metadata = policyName is null
            ? EndpointMetadataCollection.Empty
            : new EndpointMetadataCollection(new AuthorizeAttribute { Policy = policyName });
        httpContext.SetEndpoint(new Endpoint(null, metadata, "test"));
        httpContext.Response.Body = new MemoryStream();
        return httpContext;
    }

    private static AuthorizationPolicy Policy() => new AuthorizationPolicyBuilder().RequireAssertion(_ => true).Build();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Authorization")]
    public async Task HandleAsyncForbiddenAnswers403WithTheRequestReferenceAndThePermissionNeeded()
    {
        var context = BuildContext("ui-feedback:write");
        var sut = new ProblemAuthorizationResultHandler(NullLogger<ProblemAuthorizationResultHandler>.Instance);
        var nextCalled = false;

        await sut.HandleAsync(_ => { nextCalled = true; return Task.CompletedTask; }, context, Policy(), PolicyAuthorizationResult.Forbid());

        nextCalled.ShouldBeFalse();
        context.Response.StatusCode.ShouldBe(403);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        body.RootElement.GetProperty("referenceId").GetString().ShouldBe(context.TraceIdentifier);
        body.RootElement.GetProperty("detail").GetString().ShouldNotBeNull().ShouldContain("ui-feedback:write");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Authorization")]
    public async Task HandleAsyncSucceededContinuesToTheEndpoint()
    {
        var context = BuildContext("ui-feedback:write");
        var sut = new ProblemAuthorizationResultHandler(NullLogger<ProblemAuthorizationResultHandler>.Instance);
        var nextCalled = false;

        await sut.HandleAsync(_ => { nextCalled = true; return Task.CompletedTask; }, context, Policy(), PolicyAuthorizationResult.Success());

        nextCalled.ShouldBeTrue();
        context.Response.StatusCode.ShouldBe(200);
    }

    // FDW-8861: a scheme that recognised the request and refused it for what it sent recorded why; the host answers that refusal, its status from the message's number.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task HandleAsyncChallengedWithARecordedRefusalAnswersTheRefusalAndNotAMissingSignIn()
    {
        var context = BuildContext("datasets:write");
        AuthenticationRefusals.Record(context.Items, GenericResult.Failure(new ClientMessage(
            MessageSeverity.Warning, "CSRF protection refused a PATCH", "TEST-101505", null,
            "Origin 'http://127.0.0.1:5173' is not listed in the AllowedOrigins of Session service 'ConsoleSession'. Add it to AllowedOrigins to allow PATCH requests from it.")));
        var sut = new ProblemAuthorizationResultHandler(NullLogger<ProblemAuthorizationResultHandler>.Instance);
        var nextCalled = false;

        await sut.HandleAsync(_ => { nextCalled = true; return Task.CompletedTask; }, context, Policy(), PolicyAuthorizationResult.Challenge());

        nextCalled.ShouldBeFalse();
        context.Response.StatusCode.ShouldBe(403);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        body.RootElement.GetProperty("code").GetString().ShouldBe("TEST-101505");
        body.RootElement.GetProperty("detail").GetString().ShouldNotBeNull().ShouldContain("http://127.0.0.1:5173");
        body.RootElement.GetProperty("referenceId").GetString().ShouldBe(context.TraceIdentifier);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task HandleAsyncChallengedWithNoRecordedRefusalStillGoesToTheChallenge()
    {
        var authentication = new Mock<IAuthenticationService>();
        var context = BuildContext("datasets:write");
        context.RequestServices = new ServiceCollection().AddLogging().AddSingleton(authentication.Object).BuildServiceProvider();
        var sut = new ProblemAuthorizationResultHandler(NullLogger<ProblemAuthorizationResultHandler>.Instance);

        await sut.HandleAsync(_ => Task.CompletedTask, context, Policy(), PolicyAuthorizationResult.Challenge());

        authentication.Verify(a => a.ChallengeAsync(context, It.IsAny<string?>(), It.IsAny<AuthenticationProperties?>()), Times.Once);
        context.Response.Body.Length.ShouldBe(0);
    }
}
