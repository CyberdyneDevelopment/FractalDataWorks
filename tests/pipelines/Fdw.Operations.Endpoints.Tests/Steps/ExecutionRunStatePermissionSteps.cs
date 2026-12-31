using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Endpoints.Executions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.Steps;

/// <summary>The steps of ExecutionRunStatePermission.feature (FDW-9940): the real cancel endpoint over a caller who holds one permission.</summary>
[Binding]
internal sealed class ExecutionRunStatePermissionSteps
{
    private readonly Guid _run = Guid.CreateVersion7();
    private readonly Mock<IExecutionRunControl> _control = new(MockBehavior.Strict);
    private readonly Mock<IExecutionTracker> _tracker = new(MockBehavior.Strict);
    private string _held = string.Empty;
    private int _status;

    [Given("a signed-in caller whose only run permission is {string}")]
    public void ACallerWhoHolds(string held) => _held = held;

    [When("they ask to cancel a running run of the type {string}")]
    public async Task TheyAskToCancel(string type)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(found => found.ItemType).Returns(ExecutionItemTypes.ByName(type));
        item.SetupGet(found => found.State).Returns(ExecutionStateTypes.Running);
        _tracker.Setup(tracker => tracker.GetItem(_run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        _tracker.Setup(tracker => tracker.TransitionState(
                _run, ExecutionStateTypes.Cancelled, It.IsAny<string?>(), "dana", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _control.Setup(control => control.Cancel(_run)).Returns(Result.Succeeded());

        var users = new Mock<IUserNames>();
        users.Setup(names => names.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded("dana"));

        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, object? _, string permission) =>
                string.Equals(permission, _held, StringComparison.Ordinal) ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var endpoint = Factory.Create<Cancel>(
            context =>
            {
                context.RequestServices = new ServiceCollection().AddLogging().AddSingleton(authorization.Object).BuildServiceProvider();
                context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, Guid.CreateVersion7().ToString("D"))], "test"));
            },
            _tracker.Object, _control.Object, users.Object);
        await endpoint.HandleAsync(new ExecutionStateRequest { Id = _run }, TestContext.Current.CancellationToken);
        _status = endpoint.HttpContext.Response.StatusCode;
    }

    [Then("the cancel is {string}")]
    public void TheCancelIs(string outcome)
    {
        var made = string.Equals(outcome, "made", StringComparison.Ordinal);
        _status.ShouldBe(made ? StatusCodes.Status200OK : StatusCodes.Status403Forbidden);
        _control.Verify(control => control.Cancel(_run), made ? Times.Once() : Times.Never());
    }

    [Then("a {string} run is changed with {string} and every other type's with {string}")]
    public static void EveryTypeStatesItsPermission(string type, string permission, string others)
    {
        var types = ExecutionItemTypes.All().ToList();
        types.ShouldNotBeEmpty();
        foreach (var stated in types)
        {
            stated.ChangePermission.ShouldBe(string.Equals(stated.Name, type, StringComparison.Ordinal) ? permission : others, stated.Name);
        }
    }

    private sealed class Cancel(IExecutionTracker tracker, IExecutionRunControl control, IUserNames users)
        : CancelExecutionEndpointBase(NullLogger<CancelExecutionEndpointBase>.Instance, tracker, control, users);
}
