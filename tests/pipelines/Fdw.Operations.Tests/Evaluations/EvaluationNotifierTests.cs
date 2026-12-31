using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Notifications;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Moq;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// The notification rules a Notify policy sends: a rule of the subject's tenant and a rule of the platform send, a rule of another tenant declines and the rest still send, and a
/// rule whose tenant cannot be read fails with nothing sent.
/// </summary>
public sealed class EvaluationNotifierTests
{
    private static readonly Guid TenantA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    private readonly Mock<INotificationRuleConfigurationProvider> _rules = new();
    private readonly Mock<INotificationServiceProvider> _services = new();
    private readonly List<string> _sentOn = [];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task OnlyTheRulesOfTheSubjectsTenantAndOfThePlatformSend()
    {
        var own = Rule("own", Result<Guid>.Succeeded(TenantA));
        var other = Rule("other", Result<Guid>.Succeeded(TenantB));
        var platform = Rule("platform", Result<Guid>.Succeeded(PlatformTenants.GlobalTenant));

        var result = await Notify(TenantA, own, other, platform);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sentOn.ShouldBe(["own", "platform"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARuleOfATenantDeclinesASubjectOfTheGlobalTenant()
    {
        var other = Rule("other", Result<Guid>.Succeeded(TenantB));

        var result = await Notify(PlatformTenants.GlobalTenant, other);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sentOn.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARuleWhoseTenantCannotBeReadFailsAndNothingIsSent()
    {
        var unread = Rule("unread", Failure.From(new GenericMessage("the store refused the query")));

        var result = await Notify(TenantA, unread);

        result.IsFailure.ShouldBeTrue();
        _sentOn.ShouldBeEmpty();
    }

    private Guid Rule(string name, Result<Guid> tenant)
    {
        var rule = new NotificationRuleImplementationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, IsEnabled = true, NotificationServiceName = name, NotificationServiceType = "Console", Severity = "Info",
        };
        var channel = new Mock<INotificationService>();
        channel.Setup(c => c.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => _sentOn.Add(name))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
        _services.Setup(s => s.GetInTenant(name, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IPlatformNotification>.Succeeded(channel.Object));
        _rules.Setup(r => r.Get(rule.Id, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<INotificationRuleImplementationConfiguration>.Succeeded(rule));
        _rules.Setup(r => r.TenantOf(rule.Id, It.IsAny<CancellationToken>())).ReturnsAsync(tenant);
        return rule.Id;
    }

    private Task<Result> Notify(Guid tenant, params Guid[] rules)
        => new EvaluationNotifier(_services.Object, _rules.Object).Notify(
            tenant, rules, "Too slow", "The run took 40 minutes", new Dictionary<string, object?>(), TestContext.Current.CancellationToken);
}
