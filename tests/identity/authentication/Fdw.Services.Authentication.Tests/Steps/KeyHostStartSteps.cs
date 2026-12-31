using System.Linq;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.Users;
using Microsoft.Extensions.Hosting;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// The steps of KeyAudience.feature about a host's start (FDW-8366): the API key type's own requirements, checked by the mechanism every
/// service type collection runs before it initializes, on a host the real types registered into.
/// </summary>
[Binding]
internal sealed class KeyHostStartSteps
{
    private readonly HostApplicationBuilder _builder = Host.CreateApplicationBuilder();
    private readonly ApiKeyAuthenticationType _apiKeys = new();
    private Result<IHost>? _checked;

    [Given("a host that takes API keys")]
    public void GivenAHostThatTakesApiKeys() => _apiKeys.Register(_builder, null).IsSuccess.ShouldBeTrue();

    [Given("the host takes the users domain")]
    public void GivenTheHostTakesTheUsersDomain() => new DefaultUserServiceType().Register(_builder, null).IsSuccess.ShouldBeTrue();

    [When("the host checks what it needs at start")]
    public void WhenTheHostChecks()
    {
        using var host = _builder.Build();
        _checked = ServiceRequirements.Check(host, null, _apiKeys.Requirements, "Authentication");
    }

    [Then("the host does not start, and says why as {string} and {string}")]
    public void ThenItDoesNotStart(string first, string second)
    {
        _checked.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _checked.ShouldNotBeNull().Messages.Select(message => message.Code).ToArray().ShouldBe([first, second], ignoreOrder: true);
    }

    [Then("the host has what it needs to take API keys")]
    public void ThenItHasWhatItNeeds()
        => _checked.ShouldNotBeNull().IsSuccess.ShouldBeTrue(string.Join("; ", _checked.ShouldNotBeNull().Messages.Select(message => message.Message)));
}
