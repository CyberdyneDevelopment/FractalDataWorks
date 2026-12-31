using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests;

/// <summary>
/// FDW-6830: creating a set-password link answers a cancel as the HTTP cancel (499). Once the link exists, a cancelled email does not undo it: the answer holds the
/// link and gives the cancel as the reason it was not sent, never "the email channel did not send it".
/// </summary>
public sealed class CreatePasswordLinkCancelTests
{
    private static readonly Guid Account = new("33333333-0000-0000-0000-000000000001");
    private static readonly Guid Administrator = new("22222222-0000-0000-0000-000000000001");

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private sealed class CreatePasswordLink(IUserConfigurationProvider users, IPasswordLinkService links)
        : CreatePasswordLinkEndpointBase(users, links, NullLogger<CreatePasswordLinkEndpointBase>.Instance);

    private static void States<T>(Mock<IEffectiveSettingsProvider> settings, string name, T value)
        => settings.Setup(s => s.Read<T>(name, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Of(value)));

    private static CreatePasswordLink Endpoint(Result<PasswordLinkCreatedResult> created, INotificationDispatcher dispatcher)
    {
        var user = new Mock<IUserImplementationConfiguration>();
        user.SetupGet(u => u.Id).Returns(Account);
        user.SetupGet(u => u.Name).Returns("ada");
        user.SetupGet(u => u.Email).Returns("ada@example.test");
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(Account, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(user.Object));

        var links = new Mock<IPasswordLinkService>(MockBehavior.Strict);
        links.Setup(l => l.CreateLink(Account, Administrator, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(created);

        var admission = new Mock<ISignInMethodAdmission>(MockBehavior.Strict);
        admission.Setup(a => a.MayUse(Account, PasswordAdmission.Method, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));

        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        States(settings, SettingDefinitions.PasswordLinkLifetimeMinutes, 60);
        States(settings, SettingDefinitions.PasswordLinkUrl, "https://console.example.test/set-password");
        States(settings, SettingDefinitions.PasswordLinkNotificationChannel, "Email");

        var systemRoles = new Mock<ISystemRoleConfiguration>();
        systemRoles.Setup(r => r.IsPlatformAdmin(It.IsAny<System.Security.Claims.ClaimsPrincipal>())).Returns(true);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(Mock.Of<IAuthenticationContext>(c => c.UserId == Administrator.ToString()));

        return Factory.Create<CreatePasswordLink>(
            ctx => ctx.AddTestServices(s =>
            {
                s.AddSingleton(admission.Object);
                s.AddSingleton(settings.Object);
                s.AddSingleton(systemRoles.Object);
                s.AddSingleton(accessor.Object);
                s.AddSingleton(dispatcher);
            }),
            users.Object, links.Object);
    }

    [Fact]
    public async Task ALinkWhoseCreationWasCancelledAnswersCancelledAndSendsNothing()
    {
        var endpoint = Endpoint(Cancelled<PasswordLinkCreatedResult>(), new Mock<INotificationDispatcher>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new CreatePasswordLinkRequest { IdOrName = Account.ToString("D"), Send = true }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
    }

    [Fact]
    public async Task ALinkWhoseEmailWasCancelledIsAnsweredWithTheCancelAsTheReasonItWasNotSent()
    {
        var cancel = Cancelled<INotificationResult>();
        var dispatcher = new Mock<INotificationDispatcher>(MockBehavior.Strict);
        dispatcher.Setup(d => d.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(cancel);
        var endpoint = Endpoint(
            Result<PasswordLinkCreatedResult>.Succeeded(new PasswordLinkCreatedResult
            {
                LinkId = Guid.NewGuid(), RawToken = "one-time", ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            }),
            dispatcher.Object);

        await endpoint.HandleAsync(new CreatePasswordLinkRequest { IdOrName = Account.ToString("D"), Send = true }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Link.ShouldEndWith("#token=one-time");
        endpoint.Response.Sent.ShouldBeFalse();
        endpoint.Response.NotSentReason.ShouldNotBeNullOrEmpty();
        endpoint.Response.NotSentReason.ShouldBe(cancel.CurrentMessage);
    }
}
