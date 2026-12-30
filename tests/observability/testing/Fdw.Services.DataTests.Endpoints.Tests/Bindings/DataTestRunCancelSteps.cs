using System;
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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.DataTests.Endpoints.Tests.Bindings;

/// <summary>The steps of DataTestRunCancel.feature (FDW-9940): the real cancel endpoint over one running run.</summary>
[Binding]
internal sealed class DataTestRunCancelSteps
{
    private readonly Guid _run = Guid.CreateVersion7();
    private readonly Mock<IExecutionRunControl> _control = new(MockBehavior.Strict);
    private readonly Mock<IExecutionTracker> _tracker = new(MockBehavior.Strict);
    private string[] _held = [];
    private int _status;

    [Given("a signed-in caller with the permissions {string}")]
    public void ACallerWithThePermissions(string held) => _held = held.Split(", ");

    [When("they cancel a running run of the type {string} by the data test route")]
    public async Task TheyCancel(string type)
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
                Array.IndexOf(_held, permission) >= 0 ? AuthorizationResult.Success() : AuthorizationResult.Failed());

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

    [Then("the answer is {int} and the run is cancelled")]
    public void TheRunIsCancelled(int status)
    {
        _status.ShouldBe(status);
        _control.Verify(control => control.Cancel(_run), Times.Once());
    }

    [Then("the answer is {int} and nothing is cancelled")]
    public void NothingIsCancelled(int status)
    {
        _status.ShouldBe(status);
        _control.Verify(control => control.Cancel(_run), Times.Never());
    }

    private sealed class Cancel(IExecutionTracker tracker, IExecutionRunControl control, IUserNames users)
        : CancelDataTestRunEndpointBase(NullLogger<CancelDataTestRunEndpointBase>.Instance, tracker, control, users);
}
